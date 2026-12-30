using System;
using System.Linq;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ScholayGame
{
    /// 进房的几页（主创 2026-12-25 照样张定）：第一页只有「开房」「加入」和自己的名字；开房里再分新建和继续存档；加入里是看到的房间，
    /// 填 IP 收在「找不到房间？」。房间里面在 LanMenu.RoomPage.
    public sealed partial class LanMenu
    {
        const int RoomsPerPage = 3;
        bool roomsShown = true;
        string joining;   // the row pressed last, for 「正在连接」

        /// The pages that listen for rooms, and that go into one as soon as it answers.
        static bool Finds(Page p) => p is Page.Browse or Page.HostRun or Page.Rooms or Page.Address;

        void Browse()
        {
            LanSession.ClearLobbyStatus();   // left of one's own will: nothing to say about it
            notice = "";
            Show(Page.Browse);
        }

        void BackHome() { LanSession.Leave(); notice = ""; Show(Page.Home); }
        void BackToRooms() { if (LanSession.Connecting) LanSession.Leave(); notice = ""; Show(Page.Rooms); }

        /// Two lines in one big stone: what it does, and under it what the player needs to know before pressing.
        Button BigButton(string name, string value, string under, float y, float height, int size, Action action, bool open = true, Transform parent = null)
        {
            var button = Button(value, 36, y, 517, action, false, true, height, size);
            button.name = name;   // the words change while the focus stays
            Words(button, value, under, height, open);
            return button;
        }

        /// `open` false: greyed, yet the focus can stand on it, so a page that changes under the player never takes it away.
        void Words(Button button, string value, string under, float height, bool open)
        {
            var label = button.GetComponentInChildren<Text>();
            label.text = value;
            if (!open) { label.color = Closed; button.targetGraphic.color = new Color(1, 1, 1, .6f); }
            label.resizeTextForBestFit = true; label.resizeTextMaxSize = label.fontSize; label.resizeTextMinSize = 16;   // a name of 24 letters
            label.rectTransform.anchoredPosition = new Vector2(34, 0);
            label.rectTransform.sizeDelta = new Vector2(((RectTransform)button.transform).sizeDelta.x - 68, height);
            if (string.IsNullOrEmpty(under)) return;
            // both lines inside the groove, which is the middle two thirds of the stone
            label.resizeTextMaxSize = label.fontSize = Mathf.Min(label.fontSize, Mathf.RoundToInt(height * .28f));
            label.rectTransform.anchoredPosition = new Vector2(34, -height * .18f);
            label.rectTransform.sizeDelta = new Vector2(label.rectTransform.sizeDelta.x, height * .36f);
            var line = Label(button.transform, under, 19, open ? Muted : Closed, 34, height * .66f - 13, ((RectTransform)button.transform).sizeDelta.x - 68, 26);
            line.gameObject.name = "小字";
            line.alignment = TextAnchor.MiddleCenter;
            line.resizeTextForBestFit = true; line.resizeTextMaxSize = 19; line.resizeTextMinSize = 14;
        }
        static readonly Color Closed = new Color32(128, 118, 101, 255);

        // ------------------------------------------------------------------ 第一页
        void Browser()
        {
            NameRow();
            BigButton("开房", "开房", null, 189, 126, 42, () => { notice = ""; LanSession.ClearLobbyStatus(); Show(Page.HostRun); });
            BigButton("加入", "加入", RoomsSeen(RoomsAround), 335, 126, 42, () => { notice = ""; Show(Page.Rooms); });
            Button("返回", 36, 509, 130, BackHome, false, true, 48, 19);
        }

        static string RoomsSeen(LanRoom[] rooms) => rooms.Length == 0 ? null
            : rooms.Length == 1 ? $"看到 1 间房：{rooms[0].name}" : $"看到 {rooms.Length} 间房";

        /// 「我叫 youngp　改名」: a line to type on, kept from one day to the next.
        void NameRow()
        {
            Label(panel, "我叫", 20, Muted, 70, 114, 50, 44);
            var row = Box(panel, "名字", 122, 114, 398, 44);
            var ground = row.gameObject.AddComponent<Image>(); ground.color = Color.clear;   // takes the mouse
            var input = row.gameObject.AddComponent<InputField>();
            input.targetGraphic = ground; input.transition = Selectable.Transition.None;
            input.textComponent = Label(row, "", 25, Cream, 6, 0, 330, 44);
            input.placeholder = Label(row, "玩家", 25, Muted, 6, 0, 330, 44);
            input.shouldActivateOnSelect = false;   // confirm opens it: a gamepad passing over it must not be caught in there
            input.customCaretColor = true; input.caretColor = Gold; input.selectionColor = new Color(Amber.r, Amber.g, Amber.b, .4f);
            input.characterLimit = 24; input.text = nickname;
            input.onValueChanged.AddListener(s => nickname = s);
            input.onEndEdit.AddListener(_ => PlayerName());
            Label(row, "改名", 19, Gold, 340, 0, 58, 44).alignment = TextAnchor.MiddleRight;
            Rule(panel, 70, 159, 450, 2, StoneLine);
            LitBySelf.On(row, Rule(panel, 70, 157, 450, 4, Amber).gameObject);
            row.gameObject.AddComponent<HoverFocus>();
        }

        // ------------------------------------------------------------------ 开房
        void HostRunPage()
        {
            var saves = LanProgress.ListSlots();
            BigButton("新建一局", "新建一局", null, 143, 100, 32, () => Host(null));
            string last = saves.Length > 0 ? SaveWords(saves[0]) : null;
            BigButton("继续存档", "继续存档", saves.Length == 0 ? "还没有存档" : last != null ? "上次：" + last : null, 265, 100, 32,
                () => { if (saves.Length == 0) return; notice = ""; hostSlot = null; Show(Page.Saves); }, saves.Length > 0);
            Button("返回", 36, 509, 130, Browse, false, true, 48, 19);
        }

        /// 「第 2 章 · 阿强、小美」, null when the file cannot be read.
        static string SaveWords(string slot) => LanProgress.SaveLine(slot) is { } line ? line.where + (line.with.Length > 0 ? " · " + line.with : "") : null;

        void Saves()
        {
            if (hostSlot != null)
            {
                string slot = hostSlot, run = LanProgress.UnfinishedRun(slot);
                if (run != null)
                {
                    ResumeOrRestart(run, () => Host(slot), () => { if (LanProgress.GiveUpRun(slot)) Host(slot); else { notice = "无法读取合作战役存档。" + LanProgress.LastError; Draw(); } },
                        () => { hostSlot = null; Draw(); });
                    return;
                }
                hostSlot = null;
            }
            var saves = LanProgress.ListSlots();
            Paged(saves.Length, i =>
            {
                string slot = saves[i];
                BigButton("存档 " + slot, SaveWords(slot) ?? slot, "上次玩 " + LanProgress.SavedAt(slot).ToString("M 月 d 日 HH:mm"), 122 + i % RoomsPerPage * 106, 100, 26, () =>
                {
                    if (LanProgress.UnfinishedRun(slot) == null) { Host(slot); return; }
                    hostSlot = slot; Draw();
                });
            });
            Button("返回", 36, 509, 130, () => Show(Page.HostRun), false, true, 48, 19);
        }

        void Paged(int count, Action<int> row)
        {
            int pages = Mathf.Max(1, (count + RoomsPerPage - 1) / RoomsPerPage);
            listPage = Mathf.Min(listPage, pages - 1);
            for (int i = listPage * RoomsPerPage; i < Mathf.Min(count, (listPage + 1) * RoomsPerPage); i++) row(i);
            if (pages > 1) Button("下一页", 423, 509, 130, () => { listPage = (listPage + 1) % pages; Draw(); }, false, true, 48, 19);
        }

        // ------------------------------------------------------------------ 加入
        void RoomList()
        {
            var rooms = RoomsAround;
            Paged(rooms.Length, i =>
            {
                var room = rooms[i];
                bool other = !string.IsNullOrEmpty(room.version) && room.version != LanSession.Version;
                string under = LanSession.Connecting && joining == room.address ? "正在连接" : other ? HasNews ? "版本不同，点这里更新" : "版本不同，两边要用同一个包"
                    : $"{room.players} 人 · {(room.inGame ? "已经出发" : "等人")}";
                if (rooms.Count(r => r.name == room.name) > 1) under += " · " + room.address;   // two hosts of one name
                BigButton("房间 " + room.address, room.name + "的房间", under, 122 + i % RoomsPerPage * 106, 100, 28,
                    () => { if (!other) Join(room.address, room.port); else if (HasNews) OpenFresh(); }, !other || HasNews);
            });
            // the first room to show up takes the focus from the link that stood there alone
            if (rooms.Length > 0 && !roomsShown && focused.TryGetValue(Page.Rooms, out var on) && on == "找不到房间？") focused[Page.Rooms] = "房间 " + rooms[0].address;
            roomsShown = rooms.Length > 0;
            if (rooms.Length == 0)
                Label(panel, "正在找房间", 24, Muted, 36, 200, 517, 60).alignment = TextAnchor.MiddleCenter;
            LinkButton("找不到房间？", 446, () => { notice = ""; Show(Page.Address); });
            Button("返回", 36, 509, 130, () => { if (LanSession.Connecting) LanSession.Leave(); Browse(); }, false, true, 48, 19);
        }

        /// Words with a line under them: for the way few need.
        void LinkButton(string value, float y, Action action)
        {
            const float width = 170;
            var button = Button(value, (589 - width) / 2, y, width, action, false, true, 40, 21);
            var ground = (Image)button.targetGraphic;
            ground.sprite = null; ground.color = Color.clear; button.transition = Selectable.Transition.None;
            button.GetComponentInChildren<Text>().color = Gold;
            Rule(button.transform, 14, 37, width - 28, 2, StoneLine);
            LitBySelf.On((RectTransform)button.transform, Rule(button.transform, 8, 36, width - 16, 4, Amber).gameObject);
        }

        // ------------------------------------------------------------------ 找不到房间？
        void AddressPage()
        {
            var how = Label(panel, "两台电脑要连同一个网络，用同一个包。\n还是看不到，就填房主房间页上的「房间地址」。", 20, Cream, 50, 132, 489, 76);
            how.alignment = TextAnchor.MiddleCenter; how.lineSpacing = 1.25f;
            Field(address, "例如 192.168.1.10", 45, 36, 232, 517, s => address = s);
            foreach (var text in panel.Find("例如 192.168.1.10").GetComponentsInChildren<Text>(true)) text.fontSize = 22;
            BigButton("加入", LanSession.Connecting ? "正在连接" : "加入", null, 300, 100, 32, () => Join(address, RoomPort), !LanSession.Connecting);
            Button("返回", 36, 509, 130, BackToRooms, false, true, 48, 19);
        }
    }

    /// A control that shows the focus with a light of its own instead of the kit's lit groove or the four strips.
    internal sealed class LitBySelf : MonoBehaviour
    {
        GameObject light;
        internal bool Lit => light && light.activeInHierarchy;

        internal static void On(RectTransform control, GameObject light)
        {
            var lit = control.gameObject.AddComponent<LitBySelf>();
            lit.light = light; lit.LateUpdate();
        }

        void LateUpdate()
        {
            bool on = EventSystem.current && EventSystem.current.currentSelectedGameObject == gameObject;
            if (light && light.activeSelf != on) light.SetActive(on);
        }
    }
}
