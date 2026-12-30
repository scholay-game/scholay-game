using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace ScholayGame
{
    /// 游戏设置 · 画面 (主创 12-24 「开工」): the display's five on the left, the picture's five on the right (GraphicsSettings).
    /// Confirm steps a choice on, left and right cross between the columns (on 亮度 they move the slider).
    public sealed partial class LanMenu
    {
        const float PictureTop = 128, PictureStep = 86;
        string pictureKey;

        void DrawPicture(Button[] tabs)
        {
            var left = new Selectable[5]; var right = new Selectable[5];
            bool full = GraphicsSettings.Fullscreen;
            left[0] = Choice(false, 0, "显示方式", full ? "全屏" : "窗口", () => TryWindow(!full, GraphicsSettings.Height), !Application.isMobilePlatform);   // a phone has one window, its own size
            left[1] = Choice(false, 1, "分辨率", GraphicsSettings.Height == 0 ? "跟显示器一样" : GraphicsSettings.Height + "p",
                () => TryWindow(full, GraphicsSettings.NextHeight()), !Application.isMobilePlatform);
            left[2] = Application.isMobilePlatform ? Choice(false, 2, "垂直同步", "跟屏幕", () => { }, false)   // a phone always waits for its screen
                : OnOff(false, 2, "垂直同步", GraphicsSettings.VSync, GraphicsSettings.SetVSync);
            left[3] = Choice(false, 3, "帧率上限", GraphicsSettings.FrameCap == 0 ? "不限" : GraphicsSettings.FrameCap.ToString(),
                () => { GraphicsSettings.SetCap(GraphicsSettings.NextCap()); Draw(); }, !GraphicsSettings.VSync);
            RowName(false, 4, "亮度", true);
            left[4] = SliderBar("亮度", 262, PictureTop + 4 * PictureStep, 290, GraphicsSettings.Brightness, GraphicsSettings.SetBrightness);

            var preset = GraphicsSettings.Preset;
            right[0] = Choice(true, 0, "画质", preset switch
            {
                GraphicsSettings.Quality.High => "高", GraphicsSettings.Quality.Medium => "中", GraphicsSettings.Quality.Low => "低", _ => "自定"
            }, () =>
            {
                GraphicsSettings.SetPreset(preset switch
                {
                    GraphicsSettings.Quality.High => GraphicsSettings.Quality.Medium, GraphicsSettings.Quality.Medium => GraphicsSettings.Quality.Low, _ => GraphicsSettings.Quality.High
                });
                Draw();
            });
            right[1] = Choice(true, 1, "影子", GraphicsSettings.ShapedShadows ? "动作剪影" : "椭圆", () => { GraphicsSettings.SetShaped(!GraphicsSettings.ShapedShadows); Draw(); });
            right[2] = OnOff(true, 2, "光晕", GraphicsSettings.Glow, GraphicsSettings.SetGlow);
            right[3] = Choice(true, 3, "粒子", GraphicsSettings.FewerParticles ? "减半" : "全部", () => { GraphicsSettings.SetFewer(!GraphicsSettings.FewerParticles); Draw(); });
            right[4] = Choice(true, 4, "震屏", GraphicsSettings.ShakeStep switch { 0 => "强", 1 => "弱", _ => "关" },
                () => { GraphicsSettings.SetShake(GraphicsSettings.NextShake()); Draw(); GameFeel.Shake(.12f, .25f); });   // feel it (in a room)

            var line = Box(panel, "竖线", 619, 124, 2, 420).gameObject.AddComponent<Image>();
            line.color = new Color(StoneLine.r, StoneLine.g, StoneLine.b, .7f); line.raycastTarget = false;
            var back = Button("返回", 1056, 588, 140, () => Show(settingsOrigin), height: 48, fontSize: 20);

            Selectable Near(Selectable[] column, int from, int step)
            {
                for (int i = from; i >= 0 && i < column.Length; i += step) if (column[i].interactable) return column[i];
                return null;
            }
            for (int i = 0; i < 5; i++)
            {
                left[i].navigation = Ways(Near(left, i - 1, -1) ?? tabs[settingsTab], Near(left, i + 1, 1) ?? back, null, Near(right, i, 1));
                right[i].navigation = Ways(Near(right, i - 1, -1) ?? tabs[settingsTab], Near(right, i + 1, 1) ?? back, Near(left, i, 1), null);
            }
            for (int i = 0; i < tabs.Length; i++)
                tabs[i].navigation = Ways(null, Near(left, 0, 1), i > 0 ? tabs[i - 1] : null, i + 1 < tabs.Length ? tabs[i + 1] : null);
            back.navigation = Ways(right[4], null, left[4], null);
            pictureKey = PictureKey;
        }

        static Navigation Ways(Selectable up, Selectable down, Selectable left, Selectable right) =>
            new() { mode = Navigation.Mode.Explicit, selectOnUp = up, selectOnDown = down, selectOnLeft = left, selectOnRight = right };

        void RowName(bool right, int row, string name, bool on) =>
            Label(panel, name, 24, on ? Cream : Muted, right ? 676 : 80, PictureTop + row * PictureStep, 170, 56);

        Button Choice(bool right, int row, string name, string value, System.Action next, bool on = true)
        {
            RowName(right, row, name, on);
            var button = Button(value, right ? 880 : 282, PictureTop + row * PictureStep + 3, 250, next, false, on, 50, 20);
            button.name = name;   // a fixed name keeps the focus on it after the redraw
            if (!on) button.GetComponentInChildren<Text>().color = Muted;
            return button;
        }

        Button OnOff(bool right, int row, string name, bool on, System.Action<bool> set)
        {
            RowName(right, row, name, true);
            return Switch(name, right ? 956 : 358, PictureTop + row * PictureStep + 3, on, () => { set(!on); Draw(); });
        }

        // ---------------------------------------------------------------- a new window, ten seconds to keep it

        string TrialLine => "保留这样的画面？　" + GraphicsSettings.TrialLeft;

        void TryWindow(bool full, int height)
        {
            GraphicsSettings.Try(full, height);
            question = new Question { ask = TrialLine, yes = "保留", no = "退回",
                act = () => { GraphicsSettings.Settle(true); Draw(); }, deny = () => { GraphicsSettings.Settle(false); Draw(); } };
            Draw();
        }

        static string PictureKey => GraphicsSettings.Fullscreen + "|" + GraphicsSettings.HeightsHere().Count;

        /// The countdown of a window on trial, and a window switched outside the page (Alt+Enter, the Mac's green button).
        void WatchPicture()
        {
            if (GraphicsSettings.Trying)
            {
                if (GraphicsSettings.TrialLeft > 0 && question != null) { if (askLine) askLine.text = TrialLine; }
                else if (question != null) Answer(false);
                else GraphicsSettings.Settle(false);
            }
            else if (page == Page.Settings && question == null && pictureKey != null && pictureKey != PictureKey) Draw();
        }
    }
}
