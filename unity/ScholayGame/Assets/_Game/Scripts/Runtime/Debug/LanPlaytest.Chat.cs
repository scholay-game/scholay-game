#if DEVELOPMENT_BUILD || UNITY_EDITOR
using System.Collections;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using Kb = UnityEngine.InputSystem.Key;

namespace ScholayGame
{
    // `--scenario chat` (打字聊天, 主创 2026-12-25), two players, keys pressed on a keyboard the Input System takes for a real one:
    // 1. room page: the guest opens the box with T and types; Enter while a pinyin word is being chosen sends nothing, Enter after it does; the
    //    page underneath hears none of the keys;
    // 2. in the game: Enter opens it, J, K, Space and the arrows do nothing while it is open, nor does the Enter that shuts it; the game goes on;
    // 3. the host's cable is out: the guest's line says it is not out yet; the host talks meanwhile; back again both have both lines, once.
    public sealed partial class LanPlaytest
    {
        bool chatStarted, chatInGame;
        int chatHeard;
        TestDevices chatKeys;

        static int ChatCount(string text) => LanChat.Lines.Count(l => l.text == text);
        static LanChatLine ChatLine(string text) => LanChat.Lines.FirstOrDefault(l => l.text == text);

        bool ChatWatch()
        {
            BackCanvases();
            if (LanWorld.StoryVisible && Time.realtimeSinceStartup >= nextAdvance) { nextAdvance = Time.realtimeSinceStartup + .2f; LanWorld.TestConfirmStory(); }
            if (chatStarted) return !chatInGame || LanSession.Rejoining || LanSession.InGame;
            if (!LanSession.Active || LanSession.Slots.Count(s => s.online) < count) return false;
            chatStarted = true;
            LanChat.Said += l => { chatHeard++; Debug.Log($"[LanTest] chat: note {l.name} mine={l.mine} inGame={l.inGame}: {l.text}"); };
            StartCoroutine(ChatRun());
            return true;
        }

        void ChatType(string text) { foreach (char c in text) ChatField.TestKeys.Enqueue(new Event { type = EventType.KeyDown, character = c }); }
        static void ChatKey(KeyCode key) => ChatField.TestKeys.Enqueue(new Event { type = EventType.KeyDown, keyCode = key });

        IEnumerator ChatPress(params Kb[] keys)
        {
            InputSystem.QueueStateEvent(chatKeys.kb, new KeyboardState(keys));
            yield return null; yield return null; yield return null;
            InputSystem.QueueStateEvent(chatKeys.kb, new KeyboardState());
            yield return null; yield return null; yield return null;
        }

        IEnumerator ChatSay(string text, Kb open)
        {
            yield return ChatPress(open);
            if (!LanMenu.Typing) { Fail("chat: the box does not open"); yield break; }
            yield return null; yield return null;
            ChatType(text); yield return null; yield return null;
            ChatKey(KeyCode.Return); yield return null; yield return null; yield return null;
            if (LanMenu.Typing) Fail("chat: Enter does not send");
        }

        IEnumerator ChatUntil(System.Func<bool> done, float seconds, string what)
        {
            float until = Time.realtimeSinceStartup + seconds;
            while (!done()) { if (Time.realtimeSinceStartup > until) { Fail("chat: " + what); yield break; } yield return null; }
        }

        IEnumerator ChatPicture(string name)
        {
            if (shots == null || LobbyFilm) yield break;   // a film takes no pictures
            while (!backShot.Contains(name)) { BackPicture(name); yield return null; }
        }

        IEnumerator ChatRun()
        {
            chatKeys = new TestDevices("Chat");
            LanWorld.TestDevicesDrive = true;
            LanMenu.RoomPageForChecks();
            bool host = ordinal == 0;
            yield return new WaitForSecondsRealtime(2f);
            // ---- the room page
            var before = JsonUtility.ToJson(LanSession.Slots.First(s => s.seat == LanSession.LocalSeat));
            if (!host)
            {
                yield return ChatPress(Kb.T);
                if (!LanMenu.Typing) { Fail("chat: T does not open the box in the room"); yield break; }
                ChatField.TestComposition = "neng ting dao"; yield return null; yield return null;
                ChatKey(KeyCode.Space); ChatKey(KeyCode.Return); yield return null; yield return null;
                if (!LanMenu.Typing || LanChat.Lines.Count > 0) { Fail("chat: Enter on a pinyin word sent it"); yield break; }
                // the word is taken with Enter: its letters come, and the key itself in the same frame
                ChatField.TestComposition = ""; ChatType("能听到吗"); ChatKey(KeyCode.Return); yield return null; yield return null;
                if (!LanMenu.Typing || LanMenu.ChatTextForChecks != "能听到吗") { Fail($"chat: choosing the word left 「{LanMenu.ChatTextForChecks}」, open={LanMenu.Typing}"); yield break; }
                ChatField.TestComposition = null;
                ChatType("\ue123\u200b<b>1</b>"); yield return null; yield return null; yield return null;
                yield return ChatPress(Kb.Enter); yield return ChatPress(Kb.D); yield return ChatPress(Kb.Escape);
                if (!LanMenu.Typing || !LanSession.Active) { Fail("chat: a key went to the page below"); yield break; }
                yield return ChatPicture("room-typing");
                ChatKey(KeyCode.Return); yield return null; yield return null; yield return null;
            }
            yield return ChatUntil(() => ChatCount("能听到吗<b>1</b>") == 1 && !ChatLine("能听到吗<b>1</b>").pending, 15f, "the first line does not arrive");
            if (JsonUtility.ToJson(LanSession.Slots.First(s => s.seat == LanSession.LocalSeat)) != before) { Fail("chat: typing changed the seat"); yield break; }
            if (host) { yield return new WaitForSecondsRealtime(.4f); yield return ChatSay("能，选好人就走", Kb.T); }
            yield return ChatUntil(() => ChatCount("能，选好人就走") == 1, 15f, "the host's line does not arrive");
            yield return ChatPicture("room");
            Debug.Log("[LanTest] chat: room page done");
            yield return new WaitForSecondsRealtime(1f);
            chatInGame = true;

            // ---- in the game
            yield return ChatUntil(() => LanSession.InGame && LanWorld.Ready && LanWorld.TestSeatClip(LanSession.LocalSeat) != null && !LanWorld.StoryVisible && !LanMenu.BlocksInput && !LoadingScreen.Showing, 90f, "the game does not start");
            yield return new WaitForSecondsRealtime(2f);
            LanWorld.TestDevicesOnly();
            float At() => LanWorld.TrySeatState(LanSession.LocalSeat, out var at, out _, out _) ? at.x : 0f;
            float High() => LanWorld.TrySeatState(LanSession.LocalSeat, out var at, out _, out _) ? at.z : 0f;
            float x = At();
            yield return ChatPress(Kb.RightArrow); InputSystem.QueueStateEvent(chatKeys.kb, new KeyboardState(Kb.RightArrow));
            yield return new WaitForSecondsRealtime(.6f);
            if (Mathf.Abs(At() - x) < .3f) { Fail("chat: the keyboard does not move the hero at all"); yield break; }
            // the arrow is still down as Enter opens the box: the hero stops
            InputSystem.QueueStateEvent(chatKeys.kb, new KeyboardState(Kb.RightArrow, Kb.Enter));
            yield return null; yield return null; yield return null;
            if (!LanMenu.Typing) { Fail("chat: Enter does not open the box in play"); yield break; }
            yield return new WaitForSecondsRealtime(.6f);
            x = At(); float y = High(); string clip = LanWorld.TestSeatClip(LanSession.LocalSeat);
            foreach (var key in new[] { Kb.LeftArrow, Kb.D, Kb.J, Kb.K, Kb.L, Kb.Space, Kb.Digit1, Kb.P, Kb.C, Kb.M, Kb.E, Kb.Escape })
            {
                InputSystem.QueueStateEvent(chatKeys.kb, new KeyboardState(key));
                yield return new WaitForSecondsRealtime(.15f);
                if (Mathf.Abs(At() - x) > .05f || Mathf.Abs(High() - y) > .05f || LanWorld.TestSeatClip(LanSession.LocalSeat) != clip) { Fail($"chat: {key} reached the hero while typing: moved {At() - x:0.00}, {clip} to {LanWorld.TestSeatClip(LanSession.LocalSeat)}"); yield break; }
                if (!LanMenu.Typing) { Fail($"chat: {key} shut the box"); yield break; }
            }
            if (Time.timeScale != 1f) { Fail("chat: the game stands still"); yield break; }
            ChatType(host ? "左边那扇门打不开，记一下" : "我这边血条没掉，贴着柜子走会卡住，往左推一下又好了，记一下这个，第一章第一间"); yield return null; yield return null;
            // Enter, held on: it sends, and neither opens the box again nor does anything else, J with it
            ChatKey(KeyCode.Return);
            InputSystem.QueueStateEvent(chatKeys.kb, new KeyboardState(Kb.Enter));
            yield return null; yield return null; yield return null; yield return null;
            InputSystem.QueueStateEvent(chatKeys.kb, new KeyboardState(Kb.Enter, Kb.Escape)); yield return null; yield return null; yield return null;
            if (LanMenu.Typing || LanMenu.BlocksInput) { Fail("chat: the Enter that sent it did something else"); yield break; }
            InputSystem.QueueStateEvent(chatKeys.kb, new KeyboardState()); yield return null; yield return null;
            x = At();
            InputSystem.QueueStateEvent(chatKeys.kb, new KeyboardState(Kb.LeftArrow)); yield return new WaitForSecondsRealtime(.6f);
            InputSystem.QueueStateEvent(chatKeys.kb, new KeyboardState()); yield return null;
            if (Mathf.Abs(At() - x) < .3f) { Fail("chat: the keys do not come back"); yield break; }
            yield return ChatUntil(() => LanChat.Lines.Count == 4 && LanChat.Lines.All(l => !l.pending), 15f, "the lines in play do not arrive");
            yield return ChatPicture("play");
            foreach (string text in host ? new[] { "这个箱子按 F 没反应", "过去看看", "你那边帧数多少", "六十" } : new[] { "收到", "你先别开门", "精英那一下没有声音", "再打一次看看" })
            { yield return ChatSay(text, Kb.Enter); yield return new WaitForSecondsRealtime(.5f); }
            yield return ChatPress(Kb.Enter); ChatType(host ? "我去右边" : "这一间打完了"); yield return new WaitForSecondsRealtime(.3f);
            yield return ChatPicture("play-typing");
            LanMenu.ChatScrollForChecks(1000); yield return ChatPicture("play-back");
            ChatKey(KeyCode.Escape); yield return null; yield return null; yield return null;
            if (LanMenu.Typing || LanChat.Lines.Any(l => l.text is "我去右边" or "这一间打完了")) { Fail("chat: Esc does not throw it away"); yield break; }
            yield return ChatPress(Kb.Enter); yield return null; ChatKey(KeyCode.Return); yield return null; yield return null; yield return null;
            if (LanMenu.Typing) { Fail("chat: Enter on nothing does not shut the box"); yield break; }
            yield return ChatUntil(() => LanChat.Lines.Count == 12, 15f, "not all of the talk arrived");
            Debug.Log("[LanTest] chat: play done");
            yield return new WaitForSecondsRealtime(3f);

            // ---- the cable
            if (host)
            {
                HostSockets.TestUnplugged = true;
                yield return new WaitForSecondsRealtime(4f);
                yield return ChatSay("你掉线了？", Kb.Enter);
                yield return new WaitForSecondsRealtime(9f);
                HostSockets.TestUnplugged = false;
            }
            else
            {
                yield return ChatUntil(() => LanSession.Quiet > .3f, 20f, "the cable is not out");
                yield return ChatSay("刚才卡了一下", Kb.Enter);
                yield return ChatUntil(() => ChatLine("刚才卡了一下") is { Unsent: true }, 8f, "a line that cannot go out does not say so");
                yield return ChatPicture("unsent");
            }
            yield return ChatUntil(() => ChatCount("刚才卡了一下") == 1 && !ChatLine("刚才卡了一下").pending && ChatCount("你掉线了？") == 1, 60f, "the lines of the break do not arrive");
            yield return new WaitForSecondsRealtime(4f);
            if (LanChat.Lines.Count != 14 || chatHeard != 14 || LanChat.Lines.Select(l => l.id).Distinct().Count() != 14) { Fail($"chat: {LanChat.Lines.Count} lines, {chatHeard} notes, 14 were said"); yield break; }
            if (LanChat.Lines.Any(l => l.name != "Test " + l.seat)) { Fail("chat: a wrong name"); yield break; }
            Debug.Log("[LanTest] chat: the break's lines came once each");
            yield return new WaitForSecondsRealtime(3f);
            chatKeys.Dispose();
            Pass();
        }
    }
}
#endif
