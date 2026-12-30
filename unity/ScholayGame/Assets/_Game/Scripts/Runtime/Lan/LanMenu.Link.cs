using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace ScholayGame
{
    /// 断线的大牌子（主创 2026-12-25）：客机掉线后停在原来的画面上，说清楚是什么断了、还剩多久，自己连回去；不行才给两个大按钮。
    /// 主页的「回到刚才那局」走同一块牌子。连接那一头在 LanSession.Rejoin。
    public sealed partial class LanMenu
    {
        const float QuietSign = 3f;   // the host has said nothing for this long: the sign goes up before the connection counts as broken
        string linkKey;
        RectTransform linkBar;
        float linkBarWidth, homeSince, linkSince;
        bool linkFrozen, homeLooks;   // homeLooks: the home page is listening for the last room

        static bool InGameScene => SceneManager.GetActiveScene().name == GameScene;

        /// Puts the sign up and takes it down; true while it is up and has this frame's keys.
        bool SyncLink()
        {
            bool quiet = LanSession.Quiet > QuietSign && LanWorld.Ready && InGameScene;
            bool wanted = LanSession.Rejoining || quiet;
            if (page != Page.Link)
            {
                if (!wanted) return false;
                linkSince = Time.unscaledTime;
                focused.Remove(Page.Link);
                Show(Page.Link);
            }
            Freeze(LanSession.Rejoining && InGameScene);
            if (!wanted)
            {
                Freeze(false);
                if (LanSession.InGame) Show(InGameScene ? Page.Playing : Page.Link);   // from home the run's own start takes over (OnStarted)
                else if (InGameScene) { returnPending = true; return false; }
                else Show(LanSession.Active ? Page.Room : Page.Home);
                return page == Page.Link;
            }
            string key = $"{LanSession.Rejoining}/{LanSession.RejoinOver}/{LanSession.RejoinWhy}/{LanSession.HostSilent}/{LinkOpen}";
            if (key != linkKey)
            {
                linkKey = key; Draw();
                if (LanSession.RejoinOver) foreach (var c in controls) if (c && c.name == "再试一次") c.Select();
            }
            if (linkBar) linkBar.sizeDelta = new Vector2(linkBarWidth * LanSession.RejoinLeft, linkBar.sizeDelta.y);
            return false;
        }

        /// The world holds its last picture while the connection is gone. Co-op play never stops the clock otherwise.
        void Freeze(bool on)
        {
            if (linkFrozen == on) return;
            linkFrozen = on;
            Time.timeScale = on ? 0f : 1f;
        }

        /// The keys of the fight must not press the sign's button: it takes them only after a moment.
        bool LinkOpen => LanSession.RejoinOver || !InGameScene || Time.unscaledTime - linkSince > 6f;

        void DrawLink(RectTransform root)
        {
            bool over = LanSession.RejoinOver, home = !InGameScene;
            CenterPanel(root, "断线牌子", 640, over ? 306 : 262, 40, 36);
            string title = over ? LanSession.RejoinWhy.StartsWith("房主关掉") ? "房主关掉了房间" : home ? "没找到刚才那局" : "没连回去"
                : !LanSession.Rejoining ? "没有收到房主的消息" : home ? "正在回到刚才那局" : "连接断了，正在重连";
            Label(panel, title, 34, Cream, 20, 26, 600, 52, true).alignment = TextAnchor.MiddleCenter;
            string line = over ? title == LanSession.RejoinWhy ? "房主重新打开这个存档，就能接着回去。" : LanSession.RejoinWhy
                : !LanSession.Rejoining ? "先等一下，回来了就接着打。"
                : LanSession.HostSilent ? "房主那边没有回应，可能是房主断了。" : home ? "正在找那间房。" : "位置给你留着，连上就接着打。";
            var detail = Label(panel, line, 19, Muted, 40, 84, 560, 56);
            detail.alignment = TextAnchor.MiddleCenter;
            detail.horizontalOverflow = HorizontalWrapMode.Wrap;
            linkBar = null;
            if (over)
            {
                Button("再试一次", 40, 172, 270, () => { linkSince = Time.unscaledTime; LanSession.TryAgain(); }, true, true, 76, 27);
                Button("回主页", 330, 172, 270, LinkHome, false, true, 76, 27);
                return;
            }
            if (LanSession.Rejoining)
            {   // the time left runs out along a groove: no spinner that turns for ever
                linkBarWidth = 480;
                Rule(panel, 80, 156, linkBarWidth, 8, new Color32(20, 20, 18, 255));
                linkBar = Rule(panel, 80, 156, linkBarWidth * LanSession.RejoinLeft, 8, Amber);
            }
            if (LanSession.Rejoining) Button("回主页", 235, 188, 170, LinkHome, false, LinkOpen, 48, 19);
        }

        void LinkHome()
        {
            Freeze(false);
            notice = "";
            if (LanSession.Rejoining) LanSession.StopTrying(); else LanSession.HangUpQuietly();
            wasNetworkGame = false;   // the home page, not the room list
            if (InGameScene) returnPending = true;
            else Show(Page.Home);
        }

        // ------------------------------------------------------------------ 主页：回到刚才那局
        string HomeKey() => !LanSession.HasLastRoom ? "" : LanSession.LastRoomNow != null ? "here" : !homeLooks || Time.unscaledTime - homeSince < 4f ? "looking" : "gone";

        /// On top of the home page while a run was left without giving it up. Whether its room is still there is said on the
        /// button; it can be pressed either way, since a firewall may hide a room that still lets one in.
        void ReturnButton(float x, float y, float width, float height)
        {
            string state = HomeKey();
            var button = Button("回到刚才那局", x, y, width, () => { if (LanSession.ReturnToLast()) Show(Page.Link); }, true, true, height, 21);
            var label = button.GetComponentInChildren<Text>().rectTransform;
            label.anchoredPosition += new Vector2(0, 13);
            var line = Label(button.transform, state == "here" ? $"{LanSession.LastHostName} 的房间还在" : state == "looking" ? "正在找那间房" : "没看到房间，可能关了",
                15, state == "here" ? Gold : Muted, 10, height * .5f - 1, width - 20, 22);
            line.alignment = TextAnchor.MiddleCenter;
        }
    }
}
