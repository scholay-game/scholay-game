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
    // Follow a fresh campaign through the original schoolyard door. Each run records the room it actually drew.
    internal sealed class SingleExitUiPlaytest : MonoBehaviour
    {
        string output;
        bool useGamepad;
        Keyboard kb;
        Gamepad pad;
        readonly WaitForEndOfFrame rendered = new();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            var args = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(args, "-single-exit-ui");
            if (i < 0 || i + 1 >= args.Length || FindAnyObjectByType<SingleExitUiPlaytest>()) return;
            if (!args.Contains("-scholayDataPath") || File.Exists(CampaignState.SavePath))
            { Debug.LogError("[SingleExitUI] Provide an empty isolated save directory."); Application.Quit(1); return; }
            var probe = new GameObject("Single exit UI playtest").AddComponent<SingleExitUiPlaytest>();
            probe.output = Path.GetFullPath(args[i + 1]);
            probe.useGamepad = args.Contains("-single-exit-pad");
            DontDestroyOnLoad(probe.gameObject);
            Application.runInBackground = true;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
        }

        IEnumerator Start()
        {
            Directory.CreateDirectory(output);
            yield return new WaitForSecondsRealtime(.3f);
            Screen.SetResolution(960, 540, FullScreenMode.Windowed);
            kb = InputSystem.AddDevice<Keyboard>();
            pad = InputSystem.AddDevice<Gamepad>();
            LanMenu.StartSolo(0);
            yield return PlaytestReadiness.Room("campa");
            var level = FindAnyObjectByType<LevelDirector>();
            yield return ExitTo(level, "c1a");
            level = FindAnyObjectByType<LevelDirector>();
            yield return ClearWaves(level);
            yield return Claim(level);
            yield return ExitTo(level, "c1field");
            level = FindAnyObjectByType<LevelDirector>();
            yield return InspectMap("01-入门前的地图");
            var lamp = GameObject.Find("DoorLamp")?.GetComponent<SpriteRenderer>();
            var mat = GameObject.Find("DoorMat")?.GetComponent<SpriteRenderer>();
            Check(lamp && lamp.enabled && mat && mat.enabled && GameObject.Find("DoorLampLight"),
                "original painted exit lamp, light and floor marker are active");
            Check(Mathf.Abs(mat.bounds.min.y - Floor.Point(0, LevelDirector.SchoolExitMinDepth).y) < .05f &&
                Mathf.Abs(mat.bounds.max.y - Floor.Point(0, DepthBody.MaxDepth).y) < .05f,
                "exit glow occupies just the back row of tiles");
            float depth = DepthBody.MaxDepth - .15f;
            level.Player.Teleport(lamp.transform.position.x, depth, 1);
            yield return ClearWaves(level);
            yield return Until(() => GameObject.Find("清关研习"), "second room draft");
            Check(!level.Completed && CampaignState.Current.Route().RoomName(3) == "随机房间",
                "the skill draft prevents exit and leaves the room unknown");
            yield return Shot("02-操场清关研习");
            float approach = lamp.transform.position.x - 2.6f;
            level.Player.Teleport(approach, 1.2f, 1);
            yield return Claim(level);
            yield return WalkAtDoor(level, false);
            level.Player.Teleport(approach, DepthBody.MaxDepth / 2f, 1);
            yield return WalkAtDoor(level, false);
            level.Player.Teleport(approach, depth, 1);
            yield return new WaitForSecondsRealtime(4f);
            yield return Shot("03-操场原有出口");
            yield return WalkAtDoor(level, true);
            var node = CampaignState.Current.CurrentNode();
            Check(node.kind == NodeKind.Elite || node.kind == NodeKind.Fun, "exit recorded an elite or laboratory encounter");
            yield return PlaytestReadiness.Room(node.room, level);
            level = FindAnyObjectByType<LevelDirector>();
            NodeKind branch = level.Node.kind;
            Check(branch == node.kind, "loaded the encounter recorded on entering the door");
            if (branch == NodeKind.Fun)
            {
                Check(level.TotalWaves == 1 && level.Spawned.Count == 5 &&
                    level.Spawned.All(e => e && e.moveSpeed > 0 && e.attackDamage > 0), "five combatants in the laboratory");
                int hits = level.Player.HitsTaken;
                yield return Until(() => level.Player.HitsTaken > hits || level.Spawned.Any(e => e && e.Telegraphing),
                    "laboratory patrol engaged the player");
                yield return Shot("04-实验室实战");
            }
            yield return InspectMap("05-入门后的地图", branch);
            yield return ClearWaves(level);
            if (branch == NodeKind.Fun || branch == NodeKind.Elite)
                Check(ResourceField.Solo.Any(d => d.resource == StudyResource.Texts), "the cleared encounter leaves a 文献 on the floor");
            yield return Claim(level);
            level.Player.Teleport(LevelDirector.ExitX, 1.2f, 1);
            yield return Until(() =>
            {
                var next = FindAnyObjectByType<LevelDirector>();
                return next && next != level && next.Player && next.Node.kind == NodeKind.Boss;
            }, "branch reaches the boss");
            string report = $"PASS {Screen.width}x{Screen.height} original upper exit, lower and middle lanes stay in schoolyard, skill before entry, " +
                $"{(useGamepad ? "gamepad left stick" : "keyboard D")}, entered {node.room} ({branch}), linear map before/after, reached boss";
            File.WriteAllText(Path.Combine(output, "result.txt"), report + "\n");
            Debug.Log("[SingleExitUI] " + report);
            Application.Quit(0);
        }

        IEnumerator ExitTo(LevelDirector level, string room)
        {
            level.Player.Teleport(LevelDirector.ExitX, 1.2f, 1);
            yield return PlaytestReadiness.Room(room, level);
        }

        IEnumerator ClearWaves(LevelDirector level)
        {
            float deadline = Time.unscaledTime + 40f;
            while (!level.Cleared && Time.unscaledTime < deadline)
            {
                if (level.Story.Showing) level.Story.Skip();
                else foreach (var enemy in Enemy.All.ToArray())
                    if (enemy.Alive) enemy.ApplyDamage(999999, new HitInfo { damage = 999999, type = HitType.Light }, null);
                yield return null;
            }
            Check(level.Cleared, "room did not clear " + level.CurrentRoom);
        }

        // The clear no longer stops for a draft: no panel, play goes on, and the exit is open.
        IEnumerator Claim(LevelDirector level)
        {
            yield return null;
            Check(level.Cleared && !LanMenu.BlocksInput && !GameObject.Find("研习"), "clear opens the exit without a forced choice");
        }

        IEnumerator InspectMap(string name, NodeKind? destination = null)
        {
            yield return Keypress(Key.Escape);
            var mapButton = GameObject.Find("战役路线")?.GetComponent<Button>();
            Check(mapButton, "route map button in pause menu");
            // Use the actual pause-menu Tab order. After the first visit the menu remembers
            // the map button, even if the last input came from a different device.
            for (int i = 0; i < 12 && EventSystem.current.currentSelectedGameObject != mapButton.gameObject; i++)
                yield return Keypress(Key.Tab);
            Check(EventSystem.current.currentSelectedGameObject == mapButton.gameObject, "focused route map in pause menu");
            yield return Keypress(Key.Enter);
            // Match the graph through its own title. The pause button is also called 战役路线.
            var route = CampaignState.Current.Route();
            yield return Until(() => GameObject.Find(route.Title), "route map rendered");
            var map = GameObject.Find(route.Title).transform.parent;
            var labels = map.GetComponentsInChildren<Text>().Select(t => t.text).ToArray();
            Check(labels.Count(t => t == "当前位置") == 1 && !map.Find("分岔") && !map.Find("合流"), "one linear route");
            if (!destination.HasValue)
                Check(labels.Count(t => t == "随机房间") == 1 && !labels.Any(t => t.Contains("精英") || t.Contains("实验室")),
                    "a single unknown encounter before entering");
            else
            {
                string actual = destination == NodeKind.Fun ? "实验室" : "精英";
                string other = destination == NodeKind.Fun ? "精英" : "实验室";
                Check(labels.Any(t => t.Contains(actual)) && !labels.Any(t => t.Contains(other) || t == "随机房间") &&
                    route.RoomName(route.Current).Contains(actual), "only the loaded room appears on the map");
            }
            yield return Shot(name);
            yield return Keypress(Key.Escape);
            yield return Keypress(Key.Escape);
        }

        IEnumerator Keypress(Key key)
        {
            yield return rendered;
            InputSystem.QueueStateEvent(kb, new KeyboardState(key)); yield return rendered;
            InputSystem.QueueStateEvent(kb, new KeyboardState()); yield return rendered;
        }

        IEnumerator WalkAtDoor(LevelDirector level, bool enter)
        {
            float start = level.Player.Body.x;
            yield return rendered;
            if (!useGamepad) InputSystem.QueueStateEvent(kb, new KeyboardState(Key.D));
            else InputSystem.QueueStateEvent(pad, new GamepadState { leftStick = Vector2.right });
            yield return Until(() => level.Completed || (!enter && level.Player.Body.x >= LevelDirector.ExitX),
                "walked to the exit area");
            Check(level.Player.Body.x > start + .9f && level.Completed == enter, "only the back-row approach passes the door");
            InputSystem.QueueStateEvent(kb, new KeyboardState());
            InputSystem.QueueStateEvent(pad, new GamepadState());
            yield return rendered;
        }

        IEnumerator Shot(string name)
        {
            string path = Path.Combine(output, name + ".png");
            ScreenCapture.CaptureScreenshot(path);
            yield return Until(() => File.Exists(path), "capture " + name);
        }

        IEnumerator Until(Func<bool> ready, string description)
        {
            float deadline = Time.unscaledTime + 30f;
            while (!ready() && Time.unscaledTime < deadline) yield return null;
            Check(ready(), description);
        }

        void Check(bool ok, string description)
        {
            if (ok) return;
            File.WriteAllText(Path.Combine(output, "result.txt"), "FAIL " + description + "\n");
            Debug.LogError("[SingleExitUI] " + description);
            Application.Quit(1);
            throw new InvalidOperationException(description);
        }
    }
}
#endif
