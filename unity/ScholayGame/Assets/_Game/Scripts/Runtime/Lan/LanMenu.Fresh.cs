using System;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace ScholayGame
{
    /// 有新版：what is new, 更新 and 这次先不更新. Reached from the first page and from a room of another version; it never opens by
    /// itself, and nothing about an update is shown during a run (GameUpdate has the work).
    public sealed partial class LanMenu
    {
        Page freshOrigin = Page.Home;
        int freshSeen = -1;
        RectTransform freshBar;
        Text freshCount;

        static bool HasNews => GameUpdate.Now != GameUpdate.Stage.None && GameUpdate.News != null;

        void OpenFresh() { freshOrigin = page; Show(Page.Fresh); }
        void LeaveFresh() { GameUpdate.Later(); if (freshOrigin == Page.Rooms) BackToRooms(); else Show(Page.Home); }

        /// Every frame: looks for a new version outside a run and keeps what is on screen up to date.
        void SyncFresh()
        {
            if (page != Page.Home && page != Page.Fresh && !Finds(page)) return;
            GameUpdate.Tick();
            if (freshSeen != GameUpdate.Changes)
            {
                freshSeen = GameUpdate.Changes;
                if (page == Page.Home && HasNews && GameUpdate.Shown) OpenFresh();
                if (page == Page.Fresh && !HasNews) LeaveFresh();
                else if (page is Page.Fresh or Page.Home or Page.Rooms && question == null) Draw();
            }
            if (page == Page.Fresh && freshBar)
            {
                float p = GameUpdate.Progress;
                freshBar.sizeDelta = new Vector2(516 * p, freshBar.sizeDelta.y);
                freshCount.text = $"{p * GameUpdate.Mine(GameUpdate.News).size / 1e6:0} / {GameUpdate.Mine(GameUpdate.News).size / 1e6:0} MB";
            }
        }

        void Fresh()
        {
            freshBar = null; freshCount = null;
            var news = GameUpdate.News;
            if (news == null) { Button("返回", 34, 470, 522, LeaveFresh, false, true, 54, 20); return; }
            Label(panel, news.version == Application.version ? $"{news.version}  新的一包" : $"{Application.version}  →  {news.version}", 26, Gold, 34, 110, 522, 40, true).alignment = TextAnchor.MiddleCenter;
            float y = 164;
            foreach (string change in news.changes ?? Array.Empty<string>())
            {
                var lines = Wrap(change, UpdatesWidth - UpdatesIndent, UpdatesSize);
                float h = lines.Count * Mathf.Ceil(UpdatesSize * 1.45f);
                if (y + h > 356) break;
                Label(panel, "•", UpdatesSize, Gold, 34, y, UpdatesIndent, UpdatesSize * 1.4f).alignment = TextAnchor.UpperLeft;
                UpdatesStyle(Label(panel, string.Join("\n", lines), UpdatesSize, Cream, 34 + UpdatesIndent, y, UpdatesWidth - UpdatesIndent, h));
                y += h + UpdatesGap;
            }
            var stage = GameUpdate.Now;
            string say = stage switch
            {
                GameUpdate.Stage.Checking => "正在核对", GameUpdate.Stage.Unpacking => "正在解开", GameUpdate.Stage.Ready => Application.platform == RuntimePlatform.Android ? "下好了。装完自己再点开游戏。" : "下好了，重新打开就是新版。",
                GameUpdate.Stage.Failed => GameUpdate.Trouble, GameUpdate.Stage.Loading => "正在下载",
                _ => GameUpdate.NotSwapped ? "上次没换成，还是原来的版本。" : GameUpdate.NeededForCoop ? "联机要大家都更新。" : ""
            };
            var words = Label(panel, say, 18, stage == GameUpdate.Stage.Failed ? Gold : Muted, 36, 366, 518, 30);
            words.name = "Fresh status";
            words.horizontalOverflow = HorizontalWrapMode.Wrap; words.verticalOverflow = VerticalWrapMode.Overflow;
            if (stage == GameUpdate.Stage.Loading)
            {
                freshCount = Label(panel, "", 16, Muted, 336, 366, 218, 30); freshCount.alignment = TextAnchor.MiddleRight;
                Rule(panel, 36, 402, 518, 10, new Color(0, 0, 0, .55f));
                freshBar = (RectTransform)Rule(panel, 37, 403, 516, 8, Amber).transform;
            }
            if (GameUpdate.Busy)
            {
                Button("更新", 34, 424, 522, () => { }, true, false, 54, 21);
                if (stage == GameUpdate.Stage.Loading) Button("停下", 34, 486, 522, GameUpdate.Stop, false, true, 48, 19);
                else Button("停下", 34, 486, 522, () => { }, false, false, 48, 19);
                return;
            }
            if (stage == GameUpdate.Stage.Ready) Button(Application.platform == RuntimePlatform.Android ? "安装" : "重新打开", 34, 424, 522, GameUpdate.Restart, true, true, 54, 21);
            else Button(stage == GameUpdate.Stage.Failed ? "再试一次" : GameUpdate.ByTestFlight ? "去 TestFlight 更新" : "更新", 34, 424, 522, GameUpdate.Take, true, true, 54, 21);
            Button("这次先不更新", 34, 486, 522, LeaveFresh, false, true, 48, 19);
        }
    }
}
