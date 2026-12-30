#if DEVELOPMENT_BUILD || UNITY_EDITOR
using System.Collections;
using System.Linq;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.UI;
using Kb = UnityEngine.InputSystem.Key;

namespace ScholayGame
{
    // `--scenario lobby` (进房和选角, 主创 2026-12-25), two players from the home page to the camp by the menu alone:
    // the host on the keyboard, the guest on a gamepad, then the guest once more with the mouse. The guest looks at 找不到房间？, goes in, picks a
    // hero, readies, changes hero (which takes the ready back), leaves, comes back and readies again; the host goes. After every press the light
    // must be on the control expected. Then the host comes back to its save by 继续存档.
    public sealed partial class LanPlaytest
    {
        bool lobbyStarted;
        LanMenu lobbyMenu;
        static bool LobbyFilm => System.Environment.GetEnvironmentVariable("SCHOLAY_FILM") == "1";   // the short way, for the eye

        bool LobbyWatch()
        {
            BackCanvases();
            if (LanWorld.StoryVisible && Time.realtimeSinceStartup >= nextAdvance) { nextAdvance = Time.realtimeSinceStartup + .4f; LanWorld.TestConfirmStory(); }
            if (!lobbyStarted) { lobbyStarted = true; StartCoroutine(LobbyRun()); }
            return true;
        }

        string LobbyFocus => lobbyMenu ? lobbyMenu.FramedControl : null;
        static Selectable LobbyControl(string name) => FindObjectsByType<Selectable>(FindObjectsSortMode.None).FirstOrDefault(c => c.name == name || c.name.StartsWith(name) && name.EndsWith(" "));
        static string LobbySays(string name) => LobbyControl(name) is { } c ? string.Join(" / ", c.GetComponentsInChildren<Text>().Select(t => t.text)) : "";

        /// One press on the keyboard or the gamepad, at a person's pace; then the light must be on `focus`.
        IEnumerator LobbyPress(object key, string focus = null)
        {
            if (finishing) yield break;
            if (key is Kb k) { InputSystem.QueueStateEvent(chatKeys.kb, new KeyboardState(k)); yield return null; yield return null; InputSystem.QueueStateEvent(chatKeys.kb, new KeyboardState()); }
            else { InputSystem.QueueStateEvent(chatKeys.pad, new GamepadState((GamepadButton)key)); yield return null; yield return null; InputSystem.QueueStateEvent(chatKeys.pad, new GamepadState()); }
            yield return new WaitForSecondsRealtime(.55f);
            if (focus != null) yield return LobbyUntil(() => LobbyFocus == focus || focus.EndsWith(" ") && LobbyFocus?.StartsWith(focus) == true, 4f, () => $"after {key} the light is on 「{LobbyFocus}」, not 「{focus}」");
        }

        IEnumerator LobbyUntil(System.Func<bool> done, float seconds, System.Func<string> what)
        {
            float until = Time.realtimeSinceStartup + seconds;
            while (!finishing && !done()) { if (Time.realtimeSinceStartup > until) { Fail("lobby: " + what()); yield break; } yield return null; }
        }

        /// The mouse on the middle of a control: it must be what the pointer hits there.
        IEnumerator LobbyClick(string name)
        {
            yield return LobbyUntil(() => LobbyControl(name), 8f, () => $"nothing called 「{name}」 to click");
            if (finishing) yield break;
            var control = LobbyControl(name);
            var canvas = control.GetComponentInParent<Canvas>().rootCanvas;
            var rect = (RectTransform)control.transform;
            var pointer = new PointerEventData(EventSystem.current)
            { position = RectTransformUtility.WorldToScreenPoint(canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera, rect.TransformPoint(rect.rect.center)), button = PointerEventData.InputButton.Left };
            var hits = new System.Collections.Generic.List<RaycastResult>();
            EventSystem.current.RaycastAll(pointer, hits);
            var hit = hits.Count > 0 ? ExecuteEvents.GetEventHandler<IPointerClickHandler>(hits[0].gameObject) : null;
            if (hit != control.gameObject) { Fail($"lobby: the mouse at {pointer.position} on 「{name}」 hits {(hits.Count > 0 ? hits[0].gameObject.name : "nothing")}"); yield break; }
            ExecuteEvents.Execute(hit, pointer, ExecuteEvents.pointerClickHandler);
            yield return new WaitForSecondsRealtime(.7f);
        }

        IEnumerator LobbySay(string part, float seconds = 10f)
        {
            yield return LobbyUntil(() => LobbySays("房间大按钮").Contains(part), seconds, () => $"the big button says 「{LobbySays("房间大按钮")}」, not 「{part}」");
            yield return new WaitForSecondsRealtime(.25f);
        }

        static int MyHero => LanMenu.HeroOf(LanSession.LocalSeat);

        IEnumerator LobbyRun()
        {
            bool host = ordinal == 0;
            LanMenu.NameForChecks = host ? "阿强" : "小美"; LanMenu.PortForChecks = port;
            yield return LobbyUntil(() => lobbyMenu = FindAnyObjectByType<LanMenu>(), 20f, () => "no menu");
            LanMenu.RenameForChecks();
            chatKeys = new TestDevices("Lobby");
            if (shots != null)
            {   // both films start at one moment
                System.IO.Directory.CreateDirectory(shots);
                System.IO.File.WriteAllText(System.IO.Path.Combine(shots, "here-" + ordinal), "");
                yield return LobbyUntil(() => System.IO.File.Exists(System.IO.Path.Combine(shots, "here-" + (1 - ordinal))), 60f, () => "the other one is not there");
                if (LobbyFilm) BackFilm();
            }
            yield return new WaitForSecondsRealtime(1.5f);
            if (host) yield return LobbyHost(); else yield return LobbyGuest();
            if (finishing) yield break;

            yield return LobbyUntil(() => LanSession.InGame && LanWorld.Ready && !LanWorld.StoryVisible && !LoadingScreen.Showing, 90f, () => "the game does not start");
            if (LanSession.Slots.Count(s => s.online && s.ready) != 2) { Fail("lobby: not both in the game"); yield break; }
            yield return new WaitForSecondsRealtime(3.5f);
            if (WindupFilm.Current) { WindupFilm.Current.End(); yield return new WaitForSecondsRealtime(3f); }
            Debug.Log("[LanTest] lobby: in the camp by the menu alone");
            if (!host || LobbyFilm) { chatKeys.Dispose(); Pass(); yield break; }

            // ---- the save: 继续存档 says how far and with whom; the room keeps everybody's hero
            yield return LobbyUntil(() => LanSession.Slots.Count(s => s.online) == 1, 30f, () => "the guest is still in");
            LanMenu.ClimbOutForChecks();
            yield return LobbyUntil(() => LobbyControl("开房") && !LoadingScreen.Showing, 40f, () => "not back at the first page");
            yield return new WaitForSecondsRealtime(1f);
            yield return LobbyClick("开房");
            if (!LobbySays("继续存档").Contains("小美")) { Fail("lobby: 继续存档 says " + LobbySays("继续存档")); yield break; }
            yield return ChatPicture("host-run");
            yield return LobbyPress(Kb.DownArrow, "继续存档"); yield return LobbyPress(Kb.Enter, "存档 ");
            yield return ChatPicture("saves");
            yield return LobbyPress(Kb.Enter, null);
            if (LobbyControl("继续游戏")) yield return LobbyPress(Kb.Enter, null);
            yield return LobbySay("出发");
            if (!LanSession.RosterLocked || LobbyControl("雅美").interactable || !LobbySays("雅美").Contains("没来")) { Fail("lobby: the saved room says " + LobbySays("雅美")); yield break; }
            yield return ChatPicture("room-saved");
            Debug.Log("[LanTest] lobby: back in the save's room");
            chatKeys.Dispose(); Pass();
        }

        IEnumerator LobbyHost()
        {
            yield return LobbyPress(Kb.DownArrow, "局域网合作");
            yield return LobbyPress(Kb.Enter, "开房");
            yield return ChatPicture("first");
            yield return LobbyPress(Kb.UpArrow, "名字");
            yield return LobbyPress(Kb.Enter, "名字");
            if (!((InputField)LobbyControl("名字")).isFocused) { Fail("lobby: Enter does not open the name"); yield break; }
            yield return LobbyPress(Kb.Enter, "开房");
            yield return LobbyPress(Kb.Enter, "新建一局");
            yield return LobbyPress(Kb.Enter, "牛犀犀");
            yield return ChatPicture("room-empty");
            yield return LobbyPress(Kb.Enter, "房间大按钮");
            if (MyHero != 0) { Fail("lobby: the host has hero " + MyHero); yield break; }
            yield return LobbySay("等队友进来");
            yield return LobbyPress(Kb.Enter, "房间大按钮");   // greyed: nothing happens
            if (LanSession.InGame || !LanSession.Active) { Fail("lobby: a greyed button did something"); yield break; }
            yield return ChatPicture("room-alone");
            yield return LobbySay("等 小美 选人", 40f);
            yield return LobbySay("等 小美 准备", 30f);
            yield return ChatPicture("room-waits");
            yield return LobbySay("出发", 20f);
            yield return ChatPicture("room-go");
            yield return LobbySay("等 小美 准备", 20f);   // she changes hero
            if (!LobbyFilm) yield return LobbySay("等队友进来", 30f);     // and leaves
            yield return LobbySay("出发", 60f);
            if (LobbyFocus != "房间大按钮") { Fail("lobby: the light left the big button for " + LobbyFocus); yield break; }
            yield return new WaitForSecondsRealtime(1.2f);
            yield return LobbyPress(Kb.Enter);
        }

        IEnumerator LobbyGuest()
        {
            const GamepadButton A = GamepadButton.South, B = GamepadButton.East;
            yield return LobbyPress(GamepadButton.DpadDown, "局域网合作");
            yield return LobbyPress(A, "开房");
            yield return LobbyUntil(() => LobbySays("加入").Contains("阿强"), 30f, () => "加入 says " + LobbySays("加入"));
            yield return ChatPicture("first");
            yield return LobbyPress(GamepadButton.DpadDown, "加入");
            yield return LobbyPress(A, "房间 ");
            yield return ChatPicture("rooms");
            if (!LobbyFilm)
            {
                yield return LobbyPress(GamepadButton.DpadDown, "找不到房间？");
                yield return LobbyPress(A, "加入");
                yield return ChatPicture("address");
                yield return LobbyPress(B, "找不到房间？");
                yield return LobbyPress(GamepadButton.DpadUp, "房间 ");
            }
            else yield return new WaitForSecondsRealtime(1f);
            yield return LobbyPress(A, "雅美");   // 牛犀犀 is the host's
            yield return LobbySay("先选一个主角");
            if (LobbyControl("牛犀犀").interactable) { Fail("lobby: a hero already taken can be picked"); yield break; }
            yield return ChatPicture("room-pick");
            yield return LobbyPress(GamepadButton.DpadRight, "巴克");
            yield return LobbyPress(A, "房间大按钮");
            yield return LobbySay("准备");
            if (MyHero != 1) { Fail("lobby: the guest has hero " + MyHero); yield break; }
            yield return new WaitForSecondsRealtime(1.5f);
            yield return LobbyPress(A, "房间大按钮");
            yield return LobbySay("等房主出发");
            yield return ChatPicture("room-ready");
            yield return new WaitForSecondsRealtime(2f);
            yield return LobbyPress(GamepadButton.DpadLeft, "热烈");
            yield return LobbyPress(A, "房间大按钮");
            yield return LobbySay("准备");
            if (MyHero != 3 || LanSession.Slots.First(s => s.seat == LanSession.LocalSeat).ready) { Fail("lobby: changing hero left " + MyHero); yield break; }
            yield return new WaitForSecondsRealtime(1.5f);
            if (LobbyFilm) { yield return LobbyPress(A, "房间大按钮"); yield break; }
            yield return LobbyPress(GamepadButton.DpadDown, "技能配置");
            yield return LobbyPress(GamepadButton.DpadRight, "离开房间");
            yield return LobbyPress(A, "加入");
            // ---- the same with the mouse
            yield return LobbyUntil(() => LobbySays("加入").Contains("阿强"), 30f, () => "加入 says " + LobbySays("加入"));
            yield return LobbyClick("加入");
            yield return LobbyClick("房间 ");
            yield return LobbyClick("雅美");
            yield return LobbySay("准备");
            yield return LobbyClick("房间大按钮");
            yield return LobbySay("等房主出发");
            if (MyHero != 2) Fail("lobby: the mouse picked " + MyHero);
        }
    }
}
#endif
